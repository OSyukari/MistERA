--79604 悪戯なつむじ風 / 卑劣なつむじ風 (Updraft)
local s,id=GetID()
function s.initial_effect(c)
	--① Quick-Play: destroy 1 Spell/Trap opponent controls; then if an Attack Position female monster is on the field, change 1 to Defense Position
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_DESTROY+CATEGORY_POSITION)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end

function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(Card.IsType,tp,0,LOCATION_SZONE,1,nil,TYPE_SPELL+TYPE_TRAP) end
	Duel.SetOperationInfo(0,CATEGORY_DESTROY,nil,1,1-tp,LOCATION_SZONE)
end
function s.posfilter(c)
	return c:IsFaceup() and c:IsAttackPos() and Era.IsFemale(c) and c:IsCanChangePosition()
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
	local dg=Duel.SelectMatchingCard(tp,Card.IsType,tp,0,LOCATION_SZONE,1,1,nil,TYPE_SPELL+TYPE_TRAP)
	if #dg>0 then
		Duel.Destroy(dg,REASON_EFFECT)
	end
	local pg=Duel.GetMatchingGroup(s.posfilter,tp,LOCATION_MZONE,LOCATION_MZONE,nil)
	if #pg>0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_POSCHANGE)
		local tc=pg:Select(tp,1,1,nil):GetFirst()
		if tc and Duel.ChangePosition(tc,POS_FACEUP_DEFENSE)>0 then
			Era.Trigger(e:GetHandler(),"updraft",tc,0,e:GetHandler())
		end
	end
end
