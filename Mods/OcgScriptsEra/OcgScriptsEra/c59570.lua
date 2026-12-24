--59570 ハゥニィトリック・サキュバス (Hornytrick Socuteboss)
local s,id=GetID()
local SET_HORNYTRICK=SET_HORNYTRICK or 0xe7f
local SET_GHOSTRICK=SET_GHOSTRICK or 0x8d
function s.initial_effect(c)
	c:EnableReviveLimit()
	--① Reveal 1 other Ghostrick card in hand: SS monster (+ search Hornytrick S/T) or Set S/T (+ search Ghostrick monster)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_HAND)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.rvtg)
	e1:SetOperation(s.rvop)
	c:RegisterEffect(e1)
	--② Face-down Defense Position monsters you control cannot be targeted or destroyed by card effects (works face-up or face-down)
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD)
	e2:SetProperty(EFFECT_FLAG_SET_AVAILABLE)
	e2:SetCode(EFFECT_CANNOT_BE_EFFECT_TARGET)
	e2:SetRange(LOCATION_MZONE)
	e2:SetTargetRange(LOCATION_MZONE,0)
	e2:SetTarget(s.prottg)
	e2:SetValue(aux.tgoval)
	c:RegisterEffect(e2)
	local e2b=e2:Clone()
	e2b:SetCode(EFFECT_INDESTRUCTABLE_EFFECT)
	e2b:SetValue(1)
	c:RegisterEffect(e2b)
	--③ GY: Target 1 other Ghostrick card in GY/banishment; shuffle self into Deck and add target to hand
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,3))
	e3:SetCategory(CATEGORY_TODECK+CATEGORY_TOHAND)
	e3:SetType(EFFECT_TYPE_IGNITION)
	e3:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e3:SetRange(LOCATION_GRAVE)
	e3:SetCountLimit(1,id+100000)
	e3:SetTarget(s.thtg)
	e3:SetOperation(s.thop)
	c:RegisterEffect(e3)
	--④ End Phase reaction: dream prank on opponent's face-down Defense Position gendered monsters (works face-up or face-down)
	if not s.global_check then
		s.global_check=true
		local ge=Effect.CreateEffect(c)
		ge:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
		ge:SetCode(EVENT_PHASE+PHASE_END)
		ge:SetCountLimit(1)
		ge:SetOperation(s.reactop)
		Duel.RegisterEffect(ge,0)
	end
end
function s.rvfilter(c,e,tp)
	if not c:IsSetCard(SET_GHOSTRICK) or c:IsCode(id) or c:IsPublic() then return false end
	if c:IsType(TYPE_MONSTER) then
		return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
			and c:IsCanBeSpecialSummoned(e,0,tp,true,false,POS_DEFENSE)
	end
	return c:IsType(TYPE_SPELL+TYPE_TRAP) and c:IsSSetable()
end
function s.rvtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.rvfilter,tp,LOCATION_HAND,0,1,nil,e,tp) end
end
function s.htstfilter(c)
	return c:IsSetCard(SET_HORNYTRICK) and c:IsType(TYPE_SPELL+TYPE_TRAP) and c:IsAbleToHand()
end
function s.gtmonfilter(c)
	return c:IsSetCard(SET_GHOSTRICK) and c:IsType(TYPE_MONSTER) and c:IsAbleToHand()
end
function s.rvop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_CONFIRM)
	local tc=Duel.SelectMatchingCard(tp,s.rvfilter,tp,LOCATION_HAND,0,1,1,nil,e,tp):GetFirst()
	if not tc then return end
	Duel.ConfirmCards(1-tp,tc)
	if tc:IsType(TYPE_MONSTER) then
		if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
		local opt=Duel.SelectOption(tp,aux.Stringid(id,1),aux.Stringid(id,2))
		local pos=opt==0 and POS_FACEUP_DEFENSE or POS_FACEDOWN_DEFENSE
		if Duel.SpecialSummon(tc,0,tp,tp,true,false,pos)>0 then
			if pos==POS_FACEDOWN_DEFENSE then Duel.ConfirmCards(1-tp,tc) end
			local g=Duel.GetMatchingGroup(s.htstfilter,tp,LOCATION_DECK,0,nil)
			if #g>0 and Duel.SelectYesNo(tp,aux.Stringid(id,4)) then
				Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
				local sg=g:Select(tp,1,1,nil)
				Duel.SendtoHand(sg,nil,REASON_EFFECT)
				Duel.ConfirmCards(1-tp,sg)
			end
		end
	elseif tc:IsType(TYPE_SPELL+TYPE_TRAP) then
		if Duel.SSet(tp,tc)>0 then
			local e1=Effect.CreateEffect(e:GetHandler())
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetProperty(EFFECT_FLAG_SET_AVAILABLE)
			e1:SetCode(EFFECT_TRAP_ACT_IN_SET_TURN)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD)
			tc:RegisterEffect(e1)
			local e2=e1:Clone()
			e2:SetCode(EFFECT_QP_ACT_IN_SET_TURN)
			tc:RegisterEffect(e2)
			local g=Duel.GetMatchingGroup(s.gtmonfilter,tp,LOCATION_DECK,0,nil)
			if #g>0 and Duel.SelectYesNo(tp,aux.Stringid(id,5)) then
				Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
				local sg=g:Select(tp,1,1,nil)
				Duel.SendtoHand(sg,nil,REASON_EFFECT)
				Duel.ConfirmCards(1-tp,sg)
			end
		end
	end
end
function s.prottg(e,c)
	return c:IsPosition(POS_FACEDOWN_DEFENSE)
end
function s.thfilter(c)
	return c:IsSetCard(SET_GHOSTRICK) and (c:IsLocation(LOCATION_GRAVE) or c:IsFaceup()) and c:IsAbleToHand()
end
function s.thtg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	local c=e:GetHandler()
	if chkc then return chkc:IsControler(tp) and chkc:IsLocation(LOCATION_GRAVE+LOCATION_REMOVED) and chkc~=c and s.thfilter(chkc) end
	if chk==0 then return c:IsAbleToDeck()
		and Duel.IsExistingTarget(s.thfilter,tp,LOCATION_GRAVE+LOCATION_REMOVED,0,1,c) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectTarget(tp,s.thfilter,tp,LOCATION_GRAVE+LOCATION_REMOVED,0,1,1,c)
	Duel.SetOperationInfo(0,CATEGORY_TODECK,c,1,0,0)
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,g,1,0,0)
end
function s.thop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local tc=Duel.GetFirstTarget()
	if c:IsRelateToEffect(e) and Duel.SendtoDeck(c,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)>0
		and tc and tc:IsRelateToEffect(e) then
		Duel.SendtoHand(tc,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,tc)
	end
end
function s.reactfilter(c)
	return c:IsPosition(POS_FACEDOWN_DEFENSE) and Era.IsGendered(c)
end
function s.reactop(e,tp,eg,ep,ev,re,r,rp)
	for p=0,1 do
		local mine=Duel.GetMatchingGroup(function(mc) return mc:GetOriginalCode()==id end,p,LOCATION_MZONE,0,nil)
		if #mine>0 then
			local targets=Duel.GetMatchingGroup(s.reactfilter,p,0,LOCATION_MZONE,nil)
			for mc in aux.Next(mine) do
				for tc in aux.Next(targets) do
					if Era.Gender(tc)==ERA_GENDER_FEMALE then
						Era.Trigger(mc,"prank_f",tc,0,mc,p)
					else
						Era.Trigger(mc,"prank_m",tc,0,mc,p)
					end
				end
			end
		end
	end
end
