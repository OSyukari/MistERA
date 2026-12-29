--AliVe♡Twin Channel (eraOCG2 79695)
local s,id=c79695,79695
function s.initial_effect(c)
	--Activate (1 per turn; JP 79695 L100-104 has no narration or EROTIC_MOVE on activation)
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_ACTIVATE)
	e0:SetCode(EVENT_FREE_CHAIN)
	e0:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	c:RegisterEffect(e0)
	--① Activate "Live♥Do" Traps from hand
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetCode(EFFECT_TRAP_ACT_IN_HAND)
	e1:SetRange(LOCATION_FZONE)
	e1:SetTargetRange(LOCATION_HAND,0)
	e1:SetTarget(aux.TargetBoolFunction(Card.IsSetCard,SET_LIVEDO))
	c:RegisterEffect(e1)
	--② Opponent monsters change to Attack Position and must attack if able
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD)
	e2:SetCode(EFFECT_SET_POSITION)
	e2:SetRange(LOCATION_FZONE)
	e2:SetTargetRange(0,LOCATION_MZONE)
	e2:SetValue(POS_FACEUP_ATTACK)
	c:RegisterEffect(e2)
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_FIELD)
	e3:SetCode(EFFECT_MUST_ATTACK)
	e3:SetRange(LOCATION_FZONE)
	e3:SetTargetRange(0,LOCATION_MZONE)
	c:RegisterEffect(e3)
	--③ Opponent declares direct attack -> opp loses 200 LP, you gain 200 LP
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e4:SetCode(EVENT_ATTACK_ANNOUNCE)
	e4:SetRange(LOCATION_FZONE)
	e4:SetCondition(s.feecon)
	e4:SetOperation(s.feeop)
	c:RegisterEffect(e4)
	--End Phase reaction: JP 79695 L123-156 (リアクション効果)
	--Loops controller's S/T Zone slots 0..4: Ki-sikil / Lil-la (催眠自発自慰, 100) and other face-up female monsters (全身愛撫, 100).
	local e5=Effect.CreateEffect(c)
	e5:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e5:SetCode(EVENT_PHASE+PHASE_END)
	e5:SetRange(LOCATION_FZONE)
	e5:SetCountLimit(1)
	e5:SetOperation(s.reactop)
	c:RegisterEffect(e5)
end
function s.feecon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetAttacker():IsControler(1-tp) and Duel.GetAttackTarget()==nil
end
function s.feeop(e,tp,eg,ep,ev,re,r,rp)
	-- JP 79695 L113: narration-only viewing fee cue.
	Stage.Notify("duel:79695:fee",tp,79695,0,0)
	Duel.SetLP(1-tp,math.max(0,Duel.GetLP(1-tp)-200))
	Duel.Recover(tp,200,REASON_EFFECT)
end
function s.reactop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsFaceup() or c:IsDisabled() then return end
	for seq=0,4 do
		local tc=Duel.GetFieldCard(tp,LOCATION_SZONE,seq)
		if tc and tc:IsFaceup() then
			if tc:IsCode(59645,36326160,9205573,59663) then
				Era.Trigger(c,"channel_kisikil",tc,100)
			elseif tc:IsCode(59646,73810864,36609518,59664) then
				Era.Trigger(c,"channel_lilla",tc,100)
			elseif Era.IsFemale(tc) then
				Era.Trigger(c,"channel_captive",tc,100)
			end
		end
	end
end
