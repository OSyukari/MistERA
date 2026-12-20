--ドラゴンメイドの夜のお勤め (Dragonmaid's Nightly Service)
function c79690.initial_effect(c)
	--① Activate: optional search 1 "Dragonmaid" monster from Deck
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,79690+EFFECT_COUNT_CODE_OATH)
	e1:SetOperation(c79690.activate)
	c:RegisterEffect(e1)
	--② Once per turn, during your End Phase: all face-up "Dragonmaid" Xyz Monsters you control gain +1 Xyz material and change to Attack Position
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(79690,1))
	e2:SetCategory(CATEGORY_POSITION)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetCode(EVENT_PHASE+PHASE_END)
	e2:SetRange(LOCATION_SZONE)
	e2:SetCountLimit(1)
	e2:SetCondition(c79690.epcon)
	e2:SetTarget(c79690.eptg)
	e2:SetOperation(c79690.epop)
	c:RegisterEffect(e2)
end
function c79690.thfilter(c)
	return c:IsSetCard(SET_DRAGONMAID) and c:IsType(TYPE_MONSTER) and c:IsAbleToHand()
end
function c79690.activate(e,tp,eg,ep,ev,re,r,rp)
	local g=Duel.GetMatchingGroup(c79690.thfilter,tp,LOCATION_DECK,0,nil)
	if #g>0 and Duel.SelectYesNo(tp,aux.Stringid(79690,0)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local sg=g:Select(tp,1,1,nil)
		Duel.SendtoHand(sg,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,sg)
	end
end
function c79690.xyzfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_DRAGONMAID) and c:IsType(TYPE_XYZ)
end
function c79690.epcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetTurnPlayer()==tp
end
function c79690.eptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c79690.xyzfilter,tp,LOCATION_MZONE,0,1,nil) end
end
function c79690.epop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	local g=Duel.GetMatchingGroup(c79690.xyzfilter,tp,LOCATION_MZONE,0,nil)
	for tc in aux.Next(g) do
		Era.AddXyzMaterial(tc,tp,1)
		if tc:IsDefensePos() then
			Duel.ChangePosition(tc,POS_FACEUP_ATTACK)
		end
		Era.Trigger(c,"service",tc,0,tc)
	end
end
