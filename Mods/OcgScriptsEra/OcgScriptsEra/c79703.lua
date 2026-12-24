--淫教夜宴の淫画 / 淫教夜宴的淫画 / Painting of the Lewd Cult Banquet
local s,id=GetID()
local PAINTING_MONSTERS={79701,79702,79703,79704,79705,99710}
function s.initial_effect(c)
	--① Activate: SS self as Effect Monster (Spellcaster/LIGHT/Lv4/1400/1400), optionally search monster-summoning Painting & SS opp female with negated effects
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.sptg)
	e1:SetOperation(s.spop)
	c:RegisterEffect(e1)
	--② Main Phase: send any number of "Painting" monsters you control to GY; steal/revive opp female monster with Level <= sent * 4
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_TOGRAVE+CATEGORY_CONTROL+CATEGORY_SPECIAL_SUMMON)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,id+100000)
	e2:SetTarget(s.cttg)
	e2:SetOperation(s.ctop)
	c:RegisterEffect(e2)
end
function s.canSummon(tp)
	return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsPlayerCanSpecialSummonMonster(tp,id,SET_ERA_PAINTING,TYPE_MONSTER+TYPE_EFFECT,1400,1400,4,RACE_SPELLCASTER,ATTRIBUTE_LIGHT)
end
function s.thfilter(tc)
	return tc:IsSetCard(SET_ERA_PAINTING) and tc:IsCode(table.unpack(PAINTING_MONSTERS)) and tc:IsAbleToHand()
end
function s.oppspfilter(tc,e,tp)
	return tc:IsType(TYPE_MONSTER) and Era.IsFemale(tc) and tc:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP,1-tp)
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return s.canSummon(tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,e:GetHandler(),1,0,0)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not s.canSummon(tp) then return end
	c:AddMonsterAttribute(TYPE_EFFECT,ATTRIBUTE_LIGHT,RACE_SPELLCASTER,4,1400,1400)
	if Duel.SpecialSummon(c,0,tp,tp,true,false,POS_FACEUP)==0 then return end
	if Duel.IsExistingMatchingCard(s.thfilter,tp,LOCATION_DECK,0,1,nil)
		and Duel.SelectYesNo(tp,aux.Stringid(id,2)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local hg=Duel.SelectMatchingCard(tp,s.thfilter,tp,LOCATION_DECK,0,1,1,nil)
		if #hg>0 and Duel.SendtoHand(hg,nil,REASON_EFFECT)>0 then
			Duel.ConfirmCards(1-tp,hg)
			if Duel.GetLocationCount(1-tp,LOCATION_MZONE)>0
				and Duel.IsExistingMatchingCard(aux.NecroValleyFilter(s.oppspfilter),tp,0,LOCATION_DECK+LOCATION_GRAVE,1,nil,e,tp) then
				Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
				local sc=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.oppspfilter),tp,0,LOCATION_DECK+LOCATION_GRAVE,1,1,nil,e,tp):GetFirst()
				if sc and Duel.SpecialSummonStep(sc,0,tp,1-tp,false,false,POS_FACEUP) then
					local d1=Effect.CreateEffect(c)
					d1:SetType(EFFECT_TYPE_SINGLE)
					d1:SetCode(EFFECT_DISABLE)
					d1:SetReset(RESET_EVENT+RESETS_STANDARD)
					sc:RegisterEffect(d1)
					local d2=Effect.CreateEffect(c)
					d2:SetType(EFFECT_TYPE_SINGLE)
					d2:SetCode(EFFECT_DISABLE_EFFECT)
					d2:SetValue(RESET_TURN_SET)
					d2:SetReset(RESET_EVENT+RESETS_STANDARD)
					sc:RegisterEffect(d2)
				end
				Duel.SpecialSummonComplete()
			end
		end
	end
end
function s.sendfilter(tc)
	return tc:IsFaceup() and tc:IsSetCard(SET_ERA_PAINTING) and tc:IsAbleToGrave()
end
function s.stealfilter(tc,e,tp,maxlv)
	if not (tc:IsType(TYPE_MONSTER) and Era.IsFemale(tc) and tc:GetLevel()>0 and tc:IsLevelBelow(maxlv)) then return false end
	if tc:IsLocation(LOCATION_MZONE) then
		return tc:IsFaceup() and tc:IsControlerCanBeChanged()
	else
		return tc:IsCanBeSpecialSummoned(e,0,tp,true,false,POS_FACEUP,tp)
	end
end
function s.cttg(e,tp,eg,ep,ev,re,r,rp,chk)
	local sg=Duel.GetMatchingGroup(s.sendfilter,tp,LOCATION_MZONE,0,nil)
	local maxlv=#sg*4
	if chk==0 then return #sg>0 and Duel.IsExistingMatchingCard(s.stealfilter,tp,0,LOCATION_MZONE+LOCATION_GRAVE,1,nil,e,tp,maxlv) end
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,tp,LOCATION_MZONE)
end
function s.ctop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local sg=Duel.GetMatchingGroup(s.sendfilter,tp,LOCATION_MZONE,0,nil)
	if #sg==0 then return end
	--Determine minimum cards needed so at least 1 target exists
	local minct=1
	while minct<=#sg and not Duel.IsExistingMatchingCard(aux.NecroValleyFilter(s.stealfilter),tp,0,LOCATION_MZONE+LOCATION_GRAVE,1,nil,e,tp,minct*4) do
		minct=minct+1
	end
	if minct>#sg then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local tg=sg:Select(tp,minct,#sg,nil)
	local ct=Duel.SendtoGrave(tg,REASON_EFFECT)
	if ct<=0 then return end
	local maxlv=ct*4
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SELECT)
	local tc=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.stealfilter),tp,0,LOCATION_MZONE+LOCATION_GRAVE,1,1,nil,e,tp,maxlv):GetFirst()
	if not tc then return end
	local ok=false
	if tc:IsLocation(LOCATION_MZONE) then
		ok=Duel.GetControl(tc,tp)
	else
		ok=Duel.SpecialSummon(tc,0,tp,tp,true,false,POS_FACEUP)>0
	end
	if ok then
		Era.GrantTouch(tc,false)
		Era.Trigger(c,"banquet_capture",tc,500)
	end
end
