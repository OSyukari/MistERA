--ドラグマーラ・サバト (Dogmarra Sabbat)
function c79775.initial_effect(c)
	--① HOPT: Tribute female monsters from either field (count * 4 == Level) to Ritual Summon 1 "Dogmarra" Ritual Monster from hand/GY ignoring summoning conditions
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_RELEASE)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,79775)
	e1:SetTarget(c79775.target)
	e1:SetOperation(c79775.activate)
	c:RegisterEffect(e1)
	--② Opponent's End Phase (HOPT), in GY: place 1 female monster from your GY on the bottom of the Deck; add this card to hand
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_TODECK+CATEGORY_TOHAND)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetCode(EVENT_PHASE+PHASE_END)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,79775+200000000)
	e2:SetCondition(c79775.thcon)
	e2:SetTarget(c79775.thtg)
	e2:SetOperation(c79775.thop)
	c:RegisterEffect(e2)
end
function c79775.matfilter(c)
	return Era.FemaleFilter(c) and c:IsReleasableByEffect()
end
function c79775.ritfilter(c,e,tp,mg)
	if not (c:IsSetCard(SET_DOGMARRA) and c:IsType(TYPE_RITUAL) and c:IsType(TYPE_MONSTER)) then return false end
	if not c:IsCanBeSpecialSummoned(e,SUMMON_TYPE_RITUAL,tp,true,true) then return false end
	local lv=c:GetLevel()
	if lv<=0 or lv%4~=0 then return false end
	local need=lv//4
	return mg:Filter(Card.IsCanBeRitualMaterial,nil,c):CheckSubGroup(c79775.mzcheck,need,need,tp)
end
function c79775.mzcheck(g,tp)
	return Duel.GetMZoneCount(tp,g)>0
end
function c79775.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		local mg=Duel.GetMatchingGroup(c79775.matfilter,tp,LOCATION_MZONE,LOCATION_MZONE,nil)
		return Duel.IsExistingMatchingCard(c79775.ritfilter,tp,LOCATION_HAND+LOCATION_GRAVE,0,1,nil,e,tp,mg)
	end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_HAND+LOCATION_GRAVE)
end
function c79775.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local mg=Duel.GetMatchingGroup(c79775.matfilter,tp,LOCATION_MZONE,LOCATION_MZONE,nil)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local tg=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(c79775.ritfilter),tp,LOCATION_HAND+LOCATION_GRAVE,0,1,1,nil,e,tp,mg)
	local tc=tg:GetFirst()
	if not tc then return end
	local need=tc:GetLevel()//4
	mg=mg:Filter(Card.IsCanBeRitualMaterial,nil,tc)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RELEASE)
	local mat=mg:SelectSubGroup(tp,c79775.mzcheck,false,need,need,tp)
	if not mat or #mat~=need then return end
	tc:SetMaterial(mat)
	if Duel.Release(mat,REASON_EFFECT+REASON_MATERIAL+REASON_RITUAL)==need then
		Duel.BreakEffect()
		if Duel.SpecialSummon(tc,SUMMON_TYPE_RITUAL,tp,tp,true,true,POS_FACEUP)>0 then
			tc:CompleteProcedure()
			for mc in aux.Next(mat) do
				Era.Trigger(c,"ritual",mc,#mat,tc)
			end
		end
	end
end
function c79775.thcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetTurnPlayer()==1-tp
end
function c79775.gyfemfilter(c)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c) and c:IsAbleToDeck()
end
function c79775.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsAbleToHand()
		and Duel.IsExistingMatchingCard(c79775.gyfemfilter,tp,LOCATION_GRAVE,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TODECK,nil,1,tp,LOCATION_GRAVE)
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,c,1,0,0)
end
function c79775.thop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(c79775.gyfemfilter),tp,LOCATION_GRAVE,0,1,1,nil)
	if #g>0 and Duel.SendtoDeck(g,nil,SEQ_DECKBOTTOM,REASON_EFFECT)>0 and c:IsRelateToEffect(e) then
		Duel.SendtoHand(c,nil,REASON_EFFECT)
	end
end
