-- 79927 Photo Shoot.alc (撮影会.alc)
local s,id=GetID()
local SET_DOT_ALC=SET_DOT_ALC or 0xe3b
local function isEra(c) return Era.IsEraCard(c) or c:IsSetCard(SET_DOT_ALC) end

function s.initial_effect(c)
	-- ① Activate: equip 1 ".alc" Equip Spell from Deck/banished to 1 face-up female monster opponent controls; your ".alc" monsters become untargetable by opponent's effects until End Phase
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_EQUIP)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	-- ② Opponent's attack declaration while you control an "E.R.A" Equip Spell: banish self from GY; negate the attack
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,0))
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetCode(EVENT_ATTACK_ANNOUNCE)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,id+100000)
	e2:SetCondition(s.negcon)
	e2:SetCost(aux.bfgcost)
	e2:SetOperation(s.negop)
	c:RegisterEffect(e2)
end

function s.femtarget(c,eq)
	return c:IsFaceup() and Era.IsFemale(c) and eq:CheckEquipTarget(c)
end

function s.eqfilter(c,tp)
	return (c:IsLocation(LOCATION_DECK) or c:IsFaceup())
		and c:IsSetCard(SET_DOT_ALC) and c:IsType(TYPE_EQUIP) and not c:IsForbidden()
		and Duel.IsExistingMatchingCard(s.femtarget,tp,0,LOCATION_MZONE,1,nil,c)
end

function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	local need=e:GetHandler():IsLocation(LOCATION_HAND) and 1 or 0
	if chk==0 then
		return Duel.GetLocationCount(tp,LOCATION_SZONE)>need
			and Duel.IsExistingMatchingCard(s.eqfilter,tp,LOCATION_DECK+LOCATION_REMOVED,0,1,nil,tp)
	end
	Duel.SetOperationInfo(0,CATEGORY_EQUIP,nil,1,tp,LOCATION_DECK+LOCATION_REMOVED)
end

function s.activate(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_EQUIP)
	local eq=Duel.SelectMatchingCard(tp,s.eqfilter,tp,LOCATION_DECK+LOCATION_REMOVED,0,1,1,nil,tp):GetFirst()
	if not eq then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	local tc=Duel.SelectMatchingCard(tp,s.femtarget,tp,0,LOCATION_MZONE,1,1,nil,eq):GetFirst()
	if tc and Duel.Equip(tp,eq,tc) then
		Era.Trigger(e:GetHandler(),"shoot",tc,300)
		local e1=Effect.CreateEffect(e:GetHandler())
		e1:SetType(EFFECT_TYPE_FIELD)
		e1:SetCode(EFFECT_CANNOT_BE_EFFECT_TARGET)
		e1:SetProperty(EFFECT_FLAG_IGNORE_IMMUNE)
		e1:SetTargetRange(LOCATION_MZONE,0)
		e1:SetTarget(aux.TargetBoolFunction(Card.IsSetCard,SET_DOT_ALC))
		e1:SetValue(aux.tgoval)
		e1:SetReset(RESET_PHASE+PHASE_END)
		Duel.RegisterEffect(e1,tp)
	end
end

function s.eraeqfilter(c)
	return c:IsFaceup() and isEra(c) and c:IsType(TYPE_EQUIP)
end

function s.negcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetTurnPlayer()~=tp
		and Duel.IsExistingMatchingCard(s.eraeqfilter,tp,LOCATION_SZONE,0,1,nil)
end

function s.negop(e,tp,eg,ep,ev,re,r,rp)
	Duel.NegateAttack()
end
