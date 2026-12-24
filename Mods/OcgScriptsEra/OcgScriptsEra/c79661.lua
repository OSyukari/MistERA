-- おさわりマジシャン　サンセット (Groping Magician Three-Set)
local s,id=c79661,79661
local SET_GM=SET_GROPING_MAGICIAN or 0xe6d
function s.initial_effect(c)
	-- ① Target 3 "Groping Magician" monsters in your GY; SS 1, add 1 to hand, place 1 on bottom of Deck
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_TOHAND+CATEGORY_TODECK)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	-- ② GY Ignition: Tribute 1 "Groping Magician" monster you control; add this card to your hand
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_TOHAND)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,id+100000)
	e2:SetCost(s.thcost)
	e2:SetTarget(s.thtg)
	e2:SetOperation(s.thop)
	c:RegisterEffect(e2)
end
function s.gyfilter(c)
	return c:IsSetCard(SET_GM) and c:IsType(TYPE_MONSTER)
end
function s.checkgroup(g,e,tp)
	return g:IsExists(Card.IsCanBeSpecialSummoned,1,nil,e,0,tp,false,false)
		and g:IsExists(Card.IsAbleToHand,1,nil)
		and g:IsExists(Card.IsAbleToDeck,1,nil)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return false end
	local g=Duel.GetMatchingGroup(s.gyfilter,tp,LOCATION_GRAVE,0,nil)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and g:CheckSubGroup(s.checkgroup,3,3,e,tp) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TARGET)
	local sg=g:SelectSubGroup(tp,s.checkgroup,false,3,3,e,tp)
	Duel.SetTargetCard(sg)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,sg,1,tp,LOCATION_GRAVE)
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,sg,1,tp,LOCATION_GRAVE)
	Duel.SetOperationInfo(0,CATEGORY_TODECK,sg,1,tp,LOCATION_GRAVE)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local tg=Duel.GetTargetsRelateToChain()
	if #tg==0 then return end
	if Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then
		local spg=tg:Filter(Card.IsCanBeSpecialSummoned,nil,e,0,tp,false,false)
		if #spg>0 then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
			local sc=spg:Select(tp,1,1,nil):GetFirst()
			if sc and Duel.SpecialSummon(sc,0,tp,tp,false,false,POS_FACEUP)>0 then
				tg:RemoveCard(sc)
			end
		end
	end
	if #tg==0 then return end
	local thg=tg:Filter(Card.IsAbleToHand,nil)
	if #thg>0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local hc=thg:Select(tp,1,1,nil):GetFirst()
		if hc and Duel.SendtoHand(hc,nil,REASON_EFFECT)>0 then
			Duel.ConfirmCards(1-tp,hc)
			tg:RemoveCard(hc)
		end
	end
	if #tg==0 then return end
	local tdg=tg:Filter(Card.IsAbleToDeck,nil)
	if #tdg>0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
		local dc=tdg:Select(tp,1,1,nil)
		Duel.SendtoDeck(dc,nil,SEQ_DECKBOTTOM,REASON_EFFECT)
	end
end
function s.cfilter(c)
	return c:IsSetCard(SET_GM) and c:IsType(TYPE_MONSTER)
end
function s.thcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.CheckReleaseGroup(tp,s.cfilter,1,nil) end
	local g=Duel.SelectReleaseGroup(tp,s.cfilter,1,1,nil)
	Duel.Release(g,REASON_COST)
end
function s.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():IsAbleToHand() end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,e:GetHandler(),1,0,0)
end
function s.thop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) then
		Duel.SendtoHand(c,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,c)
	end
end
