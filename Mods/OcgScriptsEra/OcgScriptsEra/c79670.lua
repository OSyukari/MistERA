--79670 緊急救出依頼 (Emergency Rescue Request)
local s,id=GetID()
function s.initial_effect(c)
	--①② Share HOPT:
	--① Opponent may send 1 female card from their hand/Deck to GY: if they do, you may add 1 Goblin/Tentacle/Slime/Orc monster from Deck, and opponent may SS 1 female monster with a different name from hand/Deck; else you draw 2
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TOGRAVE+CATEGORY_TOHAND+CATEGORY_SEARCH+CATEGORY_SPECIAL_SUMMON+CATEGORY_DRAW)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	--② End Phase (GY): banish 2 female cards from opponent's GY -> add self to hand
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_REMOVE+CATEGORY_TOHAND)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetCode(EVENT_PHASE+PHASE_END)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,id)
	e2:SetTarget(s.gytg)
	e2:SetOperation(s.gyop)
	c:RegisterEffect(e2)
end

function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsPlayerCanDraw(tp,2) end
end
function s.oppsend(c)
	return Era.IsFemale(c) and c:IsAbleToGrave()
end
function s.mysearch(c)
	if not (c:IsType(TYPE_MONSTER) and c:IsAbleToHand()) then return false end
	if c:IsSetCard(SET_GOBLIN) then return true end
	if SET_TENTACLE and c:IsSetCard(SET_TENTACLE) then return true end
	if SET_SLIME and c:IsSetCard(SET_SLIME) then return true end
	if SET_ORC and c:IsSetCard(SET_ORC) then return true end
	return false
end
function s.oppss(c,e,opp,code)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c) and not c:IsCode(code)
		and c:IsCanBeSpecialSummoned(e,0,opp,false,false)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local opp=1-tp
	local og=Duel.GetMatchingGroup(s.oppsend,opp,LOCATION_HAND+LOCATION_DECK,0,nil)
	local sent=nil
	if #og>0 and Duel.SelectYesNo(opp,aux.Stringid(id,2)) then
		Duel.Hint(HINT_SELECTMSG,opp,HINTMSG_TOGRAVE)
		sent=og:Select(opp,1,1,nil):GetFirst()
		if sent and Duel.SendtoGrave(sent,REASON_EFFECT)==0 then sent=nil end
	end
	if sent then
		local code=sent:GetOriginalCode()
		local mg=Duel.GetMatchingGroup(s.mysearch,tp,LOCATION_DECK,0,nil)
		if #mg>0 and Duel.SelectYesNo(tp,aux.Stringid(id,3)) then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
			local sg=mg:Select(tp,1,1,nil)
			Duel.SendtoHand(sg,nil,REASON_EFFECT)
			Duel.ConfirmCards(opp,sg)
		end
		if Duel.GetLocationCount(opp,LOCATION_MZONE)>0 then
			local spg=Duel.GetMatchingGroup(s.oppss,opp,LOCATION_HAND+LOCATION_DECK,0,nil,e,opp,code)
			if #spg>0 and Duel.SelectYesNo(opp,aux.Stringid(id,4)) then
				Duel.Hint(HINT_SELECTMSG,opp,HINTMSG_SPSUMMON)
				local ssg=spg:Select(opp,1,1,nil)
				Duel.SpecialSummon(ssg,0,opp,opp,false,false,POS_FACEUP)
			end
		end
	else
		Duel.Draw(tp,2,REASON_EFFECT)
	end
end

function s.rmfilter(c)
	return Era.IsFemale(c) and c:IsAbleToRemove()
end
function s.gytg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsAbleToHand()
		and Duel.IsExistingMatchingCard(s.rmfilter,tp,0,LOCATION_GRAVE,2,nil) end
	Duel.SetOperationInfo(0,CATEGORY_REMOVE,nil,2,1-tp,LOCATION_GRAVE)
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,c,1,0,0)
end
function s.gyop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local rg=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.rmfilter),tp,0,LOCATION_GRAVE,2,2,nil)
	if #rg==2 and Duel.Remove(rg,POS_FACEUP,REASON_EFFECT)==2 and c:IsRelateToEffect(e) then
		Duel.SendtoHand(c,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,c)
	end
end
