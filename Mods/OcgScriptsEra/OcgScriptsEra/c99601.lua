--99601 誘催のバリア－ヒプノ・フォース (Hypno Force)
local s,id=GetID()
function s.initial_effect(c)
	--① When an opponent's monster declares an attack: negate attack & change all opponent's Attack Position monsters to Defense Position;
	--   if it was a direct attack by a female monster (while you control no monsters), during End Phase if you control no monsters, take control of all face-up Defense Position female monsters opponent controls
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_POSITION+CATEGORY_CONTROL)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_ATTACK_ANNOUNCE)
	e1:SetCondition(s.condition)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end

function s.condition(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetAttacker():IsControler(1-tp)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	local g=Duel.GetMatchingGroup(Card.IsAttackPos,tp,0,LOCATION_MZONE,nil)
	Duel.SetOperationInfo(0,CATEGORY_POSITION,g,#g,0,0)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local a=Duel.GetAttacker()
	local directFemale=(Duel.GetAttackTarget()==nil and Duel.GetFieldGroupCount(tp,LOCATION_MZONE,0)==0
		and a and a:IsFaceup() and Era.IsFemale(a))
	Duel.NegateAttack()
	local g=Duel.GetMatchingGroup(Card.IsAttackPos,tp,0,LOCATION_MZONE,nil)
	if #g>0 then
		Duel.ChangePosition(g,POS_FACEUP_DEFENSE)
	end
	if directFemale then
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
		e1:SetCode(EVENT_PHASE+PHASE_END)
		e1:SetCountLimit(1)
		e1:SetCondition(function(eff,p) return Duel.GetFieldGroupCount(p,LOCATION_MZONE,0)==0 end)
		e1:SetOperation(s.epop)
		e1:SetReset(RESET_PHASE+PHASE_END)
		Duel.RegisterEffect(e1,tp)
	end
end
function s.ctfilter(c)
	return c:IsFaceup() and c:IsDefensePos() and Era.IsFemale(c) and c:IsControlerCanBeChanged()
end
function s.epop(e,tp,eg,ep,ev,re,r,rp)
	local g=Duel.GetMatchingGroup(s.ctfilter,tp,0,LOCATION_MZONE,nil)
	if #g==0 then return end
	local ft=Duel.GetLocationCount(tp,LOCATION_MZONE)
	if #g>ft then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_CONTROL)
		g=g:Select(tp,ft,ft,nil)
	end
	if #g>0 and Duel.GetControl(g,tp) then
		for tc in aux.Next(g) do
			if tc:IsControler(tp) then Era.GrantTouch(tc) end
		end
		Era.Trigger(e:GetOwner(),"hypno_force",g,0,e:GetOwner())
	end
end
