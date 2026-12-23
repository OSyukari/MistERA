--ィークギア・フェイクペニスポーン (MadMachine Fake Penis Pawn)
function c39903.initial_effect(c)
	c:EnableCounterPermit(COUNTER_APHRODISIAC,LOCATION_ONFIELD)
	--① On Normal/Special Summon (HOPT): search 1 MadMachine monster
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_SUMMON_SUCCESS)
	e1:SetCountLimit(1,39903)
	e1:SetTarget(c39903.thtg)
	e1:SetOperation(c39903.thop)
	c:RegisterEffect(e1)
	local e1b=e1:Clone()
	e1b:SetCode(EVENT_SPSUMMON_SUCCESS)
	c:RegisterEffect(e1b)
	--② When this card attacks a Female monster (HOPT): arouse it, then place 1 Aphrodisiac Counter on 1 MadMachine card on field
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_COUNTER)
	e2:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e2:SetCode(EVENT_ATTACK_ANNOUNCE)
	e2:SetCountLimit(1,39903+100)
	e2:SetCondition(c39903.atkcon)
	e2:SetTarget(c39903.atktg)
	e2:SetOperation(c39903.atkop)
	c:RegisterEffect(e2)
end
function c39903.thfilter(c)
	return c:IsSetCard(SET_MAD_MACHINE) and c:IsType(TYPE_MONSTER) and c:IsAbleToHand()
end
function c39903.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c39903.thfilter,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
end
function c39903.thop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,c39903.thfilter,tp,LOCATION_DECK,0,1,1,nil)
	if #g>0 then
		Duel.SendtoHand(g,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,g)
	end
end
function c39903.ctfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_MAD_MACHINE)
end
function c39903.atkcon(e,tp,eg,ep,ev,re,r,rp)
	local tc=Duel.GetAttackTarget()
	return tc and tc:IsFaceup() and Era.IsFemale(tc)
end
function c39903.atktg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(c39903.ctfilter,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_COUNTER,nil,1,PLAYER_ALL,LOCATION_ONFIELD)
end
function c39903.atkop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local bc=Duel.GetAttackTarget()
	if bc and bc:IsRelateToBattle() and bc:IsFaceup() then
		-- The combatant's event precedes arousal and the separate counter selection.
		local code=Era.OriginCode(bc)
		local action
		if code==15982593 or code==52320 then
			-- JP L149–313. Legatia represents Primera and Trudea together.
			-- Snapshot the actual combatant once. A weaker Pawn skips only the scene.
			if c:GetAttack()>=bc:GetAttack() then action="legatia" end
		elseif c:GetAttack()<bc:GetAttack() then action="counter_weak"
		elseif code==59791 then action="pulse_v"
		elseif code==59792 then action="pulse"
		else action="counter" end
		if action then Era.Trigger(c,action,bc,0,c) end
		Era.SetAroused(bc,c,nil,false,c)
	end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_COUNTER)
	local g=Duel.SelectMatchingCard(tp,c39903.ctfilter,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,1,nil)
	local tc=g:GetFirst()
	if tc then
		Era.AddAphrodisiacCounter(tc,c,1,c)
	end
end
